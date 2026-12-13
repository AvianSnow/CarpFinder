# CarpFinder — Code Instructions

CarpFinder (CF) is a fork of Space Station 14 built on RobustToolbox. It uses an ECS architecture with C# on both server and client.

## Editing and Making Documents

Whenever you understand how SS14 is built and structured, add or update docs under `.agent/` (e.g. `ss14.md`). Warnings and errors to avoid are in `ss14rules.md`.

You may edit this document with any rules and information that make the project easier to work on.

Read and follow everything in this folder before making CF or upstream-touching changes.

Character builder + PF2e spawn/combat MVP notes: `character-builder.md`.

How levels stack, how things fall between them, and what the CrystallEdge port changed: `zlevels.md`.

How GOAP is laid out and how to add to it: `goap.md`. What its weights are for, and the plan for mobs casting spells: `goap-weights.md`. Where mappers place AI hints: `investigation-nodes.md`.

How a group lives as a tribe (hunger, farming, stores, talk, parley), and the language model that advises it: `society.md`.

How to test the AI, what `Skipped` really means, and what is known to fail: `ai-testing.md`. Read it before running AI tests.

Airship voyages, planets, and how random adventure sites are generated (caves, dungeons, crypts, villages, forests), with room kinds and treasure: `adventures.md`.

Map of the codebase: `codebase.md`. Start there to find something.

How to turn a Pathfinder 2e stat block into a monster: `importcreatures.md`.

The ordered feature plan is `roadmap.md`. Check it before starting a feature and tick items off when they land. What is already built, and why, is in `roadmapold.md`. It is not loaded each session, so read it when you need the history.

## Pathfinder Game Rules

CarpFinder is an action-based RPG based on the Pathfinder 2e system. Use https://2e.aonprd.com/ for rule questions (ancestries, classes, backgrounds, feats, skills, combat math, etc.).

## Building

The project takes ~5 minutes for a full build.

The raw build output is flooded with RobustToolbox warnings. To see only errors:

```bash
# Linux / bash
dotnet build -c Tools -clp:ErrorsOnly -nologo 2>&1 | grep -E ': error |Build succeeded|FAILED|Time Elapsed|[0-9]+ Error' | sort -u
```

```powershell
# PowerShell
$out = dotnet build -c Tools -clp:ErrorsOnly -nologo 2>&1; $out | Select-String -Pattern ": error |Build succeeded|FAILED|Time Elapsed|\d+ Error" | Select-Object -Unique
```

Never build only Shared: build Server, Client, or both via a normal `dotnet build`.

`MSB3027` / "file is locked" errors mean Content.Server or Content.Client is running and holding DLLs in `bin/`. Ask the user to close them; rebuilding will not help.

To build and test while the server stays up, or to test another commit beside the working tree, send the output to a folder of its own, two levels under the repo root so tests still find `Resources`. Write the path with forward slashes: Git Bash eats backslashes, and the build then fails with `Could not find a part of the path`. Delete the folder afterwards:

```bash
dotnet build Content.IntegrationTests/Content.IntegrationTests.csproj -c Tools -p:OutputPath=C:/project/CarpFinder/bin/Check/
dotnet test bin/Check/Content.IntegrationTests.dll --filter "FullyQualifiedName~TestName"
```

After XAML moves under `_CF/`, do a rebuild (not incremental) if you see `No precompiled XAML found for …`.

**XAML hot reload:** Debug/Tools can JIT-reload `.xaml` on save, but **open lobby editors are cached** — restart the client (or rebuild + restart) to see `HumanoidProfileEditor` layout changes. Closing the character window is not enough.

```bash
# Default (Tools — XAML hot reload on) — two terminals, from repo root
dotnet run --project Content.Server -c Tools
dotnet run --project Content.Client -c Tools
# or: ./runserver.sh  and  ./runclient.sh
# Rider: Content Server+Client run config (Tools)
```

## Testing

Integration tests that need a world load the meteor arena (`/Maps/Nonstations/meteor-arena.yml`). Do not build grids by hand in tests. Use `Tests/_CF/CFDevMap.Load(Pair, footprint)` to load it and find open floor. It prefers floor with no structures, and only settles for a spot with some when the footprint is too big, as the area spells' is. Keep a footprint as small as the test needs. Pass `avoidStructures: true` to fail rather than settle.

Reuse the Tools build and target the tests you need; without `-c Tools --no-build` the test run rebuilds everything in Debug (~5 min):

```bash
dotnet test Content.IntegrationTests/Content.IntegrationTests.csproj -c Tools --no-build --filter "FullyQualifiedName~TestName"
```

Real monsters get rebalanced, so a test must not pin their numbers. To check a stat block, compare the monster with its own YAML. To check a rule, make a test-only child prototype with its own fixed numbers, such as `CFCreatureTestBoar`, and keep `Test` in its id so tests that walk every monster skip it.

Pick the lightest test class that covers what changed: search the test files for `[Test]`. Do not run `SpawnAndDirtyAllEntities`, because spawning every entity takes far too long, and do not filter on `EntityTest`, which includes it.

## Searching

Repo-wide Grep times out (~54k files, mostly textures and maps). Always pass a path: `Content.Client`, `Content.Server`, `Content.Shared`, `Resources/Prototypes`, `Resources/Locale`, or `Resources/Maps` when maps are the target.

## C# Code Style

- File-scoped namespaces: `namespace Content.Shared.Example;`
- 4 spaces indentation (no tabs)
- Private fields: `_camelCase` (underscore prefix)
- Public members: `PascalCase`
- Local variables/parameters: `camelCase`
- Interfaces: `IPascalCase`, type parameters: `TPascalCase`
- Use `var` when type is apparent from the right side
- Allman braces (opening brace on new line)
- Expression-bodied members for simple properties
- Always include final newline in files
- Minimize LINQ in performance-critical paths (allocations)

## CF Code Organization Rules

**Always place CF code in `_CF/` subfolders** and prefix class names with `CF`:

| Location  | Folder                                                     | C# namespace                  |
| --------- | ---------------------------------------------------------- | ----------------------------- |
| Shared    | `Content.Shared/_CF/MyFeature/`                            | `Content.Shared.CF.MyFeature` |
| Server    | `Content.Server/_CF/MyFeature/`                            | `Content.Server.CF.MyFeature` |
| Client    | `Content.Client/_CF/MyFeature/`                            | `Content.Client.CF.MyFeature` |
| Resources | `Resources/Prototypes/_CF/`, `Resources/Locale/en-US/_CF/` | n/a                           |

Folder uses `_CF` (sorts with other fork folders). Namespace drops the underscore: `Content.*.CF.*`.

Class examples: `CFMySystem`, `CFMyServerSystem`, `CFMyClientSystem`, `CFExampleComponent`.

**XAML under `_CF/`:** Robust derives the default type from the _file path_ (`Content.Client._CF.…`). That does **not** match `Content.Client.CF.…` or a replaced upstream type. Always set `x:Class` to the real C# type. See `lobby-overlay.md`.

**Prototype IDs** — the `CF` prefix exists only to avoid name collisions with upstream:

- Prototype kind declared upstream/engine (`entity`, `reagent`, `Tag`, `job`, `soundCollection`, ...): ID **must** start with `CF` — `CFFoodBread`, `CFActionFireball` (not `ActionCFFireball`).
- Prototype kind declared in `_CF` (`cfBackground`, `cfAncestry`, custom kinds, ...): **no** extra `CF` on the instance ID unless the kind itself already encodes it — prefer plain IDs like `Fireball`, `Thief`.
- New `_CF` prototype kinds get plain camelCase names without prefix: `[Prototype("cookingRecipe")]`; check the name is not already taken by an upstream kind.
- Exceptions: IDs that intentionally reuse upstream IDs because upstream code, tests or cvars look them up (`Secret`, `DefaultMapPool`, `Empty`, `Baseline*`), `roleLoadout` for a stock job (upstream requires `Job<JobId>`; every CF job shares `CFAdventuringGear`), and existing `gameMap` IDs.
- Renaming an ID stored in the DB drops players' data unless migrated.

**Shared building blocks** (use these instead of writing new copies):

| Need | Use |
|---|---|
| Degree of success for any check | `CFDegrees.DegreeOfSuccess(d20, modifier, dc)` → `CFDegree` (`Content.Shared.CF.Checks`) |
| Roll a check | `CFDefense.Roll(random, modifier, dc)` |
| Save / Perception / skill modifier | `CFDefense.SaveModifier`, `PerceptionModifier`, `SkillModifier` with `CFDefenseType`. Add `CFConditionSystem.SkillBonus` to a skill modifier |
| Roll a save | `CFConditionSystem.RollDefense`, with the source's traits. Do not roll one with `CFDefense.Roll`, or bonuses against a trait and save upgrades are skipped |
| Proficiency rank | `CFDefense.SaveRank`, `PerceptionRank`, `AttackRank`, `ArmorRank`, `SkillRank`, `ClassDcRank`, `SpellRank`. `CFWeaponSystem.Rank` for a Strike. Never read a class's lists alone: feats raise ranks too |
| What a feat, class feature, heritage, ancestry or background gives | A `grants` list of `CFGrant` entries (`Content.Shared/_CF/Character/Grants/CFGrants.cs`), such as `!type:CFGrantBonus`. Do not add a `switch` on an id. `CFCharacterFeatureSystem` runs them |
| Heat or cold one step less severe | `!type:CFGrantTemperatureTolerance` (`heat`, `cold`, in steps; negative is worse). `CFEnvironmentRules.Eased` applies it after gear |
| Harder to Shove, Trip, Disarm, Grapple or Reposition, or better at it | `CFGrantBonus` with `stat: ManeuverDc` or `stat: Maneuvers`. `CFConditionSystem.RollSkill` reads both for an Athletics check with the attack trait |
| A scent trail, and seeing one | Every character and monster has `CFScent`, which lays `CFScentMarker` marks. The Scent sense gives `CFSmeller` and its free Sniff action, which shows them. Ported from Starlight, under `_CF/Scent/` |
| Finding creatures by hearing or scent | `!type:CFGrantSeek` (`bonus`, `rangeFeet`, `hiddenFlatDc`, `concealedFlatDc`) on `CFSeekSense`. Seek and `PassFlatCheck` read it inside the range |
| An imprecise sense for a few seconds (Antennae Sense) | `!type:CFBriefSenseEffect` (`rangeFeet`, `durationSeconds`): `BriefFeet` and `BriefUntil` on `CFSenses`, which `CFStealthSystem.Detection` reads beside `ImpreciseFeet`, so an undetected creature in range is only hidden |
| Difficult terrain, and ignoring it | `CFDifficultTerrain` (`cause`, `greater`, `magical`) on what stands on the tile, or `cfDifficultTerrain` on a `tile` prototype. `CFTerrainSystem` slows by the creature's centre: half, or a third for greater. `!type:CFGrantIgnoreTerrain` (`causes`, `nonMagicalOnly`, `featherStep`), `freeTerrainFeet` on a `CFStance`, `difficultTerrain: true` on an aura effect, `!type:CFIgnoreTerrainEffect`. Do not use stock `SpeedModifierContacts` for it |
| Falling or climbing better | `CFGrantSafeFall` (`halfDistance`, `feetLess`, `glideFeet`: Grab an Edge reaches that much further over a chasm or the void), `CFGrantClimb` (`bonus`, `successIsCritical`, `climbSpeed`). `CFZLevelDamageSystem` reads the first, `CFLadderCheckSystem` the second, on a ladder with a `dc` |
| A map with levels above or below | `CFStationZLevels` on the station with `mapsBelow` and `mapsAbove` (`Resources/Prototypes/_CF/ZLevels/test_map.yml`). `CFSharedZLevelsSystem.TryMapUp`, `TryMapDown`, `TryMove` to read and cross the stack. See `zlevels.md` |
| Something that falls, or must not | `CFZPhysics`: every mob and item has it, and so do crates, chests, barrels, seats, tables, beds and cabinets. A new piece of furniture that can be moved gets it too. `velocityGravity: false` floats, `autoStep: false` ignores stairs. A hole is an empty tile, or `CFZLevelHole`. A soft landing spot is `CFSoftSurface` |
| A creature over an opening to the level below | `CFLedgeGraceSystem`: 1 second with its z-gravity off (longer, later, for a fly Speed or flying movement), then Grab an Edge (Reflex DC 10), then the fall. The `Flying` trait never falls through one. A test that needs a creature to fall gives it `printedReflex: -60` on `CFCombatant` and waits out the grace |
| Open sky that drops into the void | `CFVoid` on the map (`CFSkyWorld` gives it to every sky map). `CFVoidSystem.OverVoid` says whether a body is over it, `Fall` drops one. Something mapped over an empty tile that must stay put, such as a cliff face, gets `CFHoldsPlace`: the engine cannot anchor anything to an empty tile |
| What a fall does | `CFFallRules.Damage(feet)`, half the feet fallen, through `CFZLevelDamageSystem`. One level is `CFFallRules.LevelFeet` (10) |
| An ability used so many times a day | `CFDailyUses` on the action entity (`uses`). `CFDailyUseSystem` counts it, a long rest gives it back, and the HUD greys it. See `Resources/Prototypes/_CF/Actions/heritages.yml` |
| A choice of energy type | `kind: DamageType` with `damageTypes` in `choices`, then a grant that reads the pick with `CFCharacterFeatureSystem.Pick`, such as `!type:CFGrantChosenResistance` |
| Adding or removing a creature trait | `!type:CFGrantTrait` with `add` and `remove` |
| An option that gives another feat, or lets the player pick one | `!type:CFGrantFeat` with the feat's id, or `kind: Feat` in `choices` with `featSlot` (`GeneralFeat`, `SkillFeat`, `ClassFeat`, `AncestryFeat`) and `featLevel`. `CFCharacterFeatureSystem.ApplyFeat` gives a feat once, and `CFSkills.ExtraFeats` is how the builder counts it as taken |
| An option that gives an animal companion, a familiar or a construct companion | `!type:CFGrantPet` with `kind`. `CFPetMath.BuildGrants` reads it, and the server spawns the body with the character |
| Something about a deity's favored weapon | `favored: true` on the deity's `CFGrantWeaponFamiliarity`, read from `CFCombatant.FavoredWeapons`. Who follows whom is `CFEmblazonSystem.DeityOf` |
| A feat that joins another subclass option (Order Explorer) | `joinsSubclass: true` on a `Feat` choice: it offers the feats of options the build lacks, and `CFClassChoices.Joined` then counts the build as having that option. `feats` on a `Feat` choice limits it to a list. A spell by that pick is `!type:CFGrantChosenFocusSpell` with `pickOf` |
| A choice from a plain list of names, and what each gives | `kind: Named` with `options` in `choices`, a `cf-pick-<name>` line in the locale, and `!type:CFGrantChosen` with the grants of each option (Basic Lesson, Witch's Armaments). Read a pick with `CFOptionChoices.NamedPrefix` in mind: it is stored as `pick:Name` |
| A hex | A spell in `Spells/Focus/hexes.yml` whose action has `CFHexSpell` (the hex cantrips get it from `CFBaseHexCantrip`) and whose `cfSpell` has the `Hex` trait: `CFWitchTest` checks the two agree. One every 6 seconds for anyone who has one, kept on `CFWitchComponent` (`CFWitchSystem.IsHex`, `HexReady`, `NoteHex`). A hex cantrip has no `focus: true` and is given with `CFGrantSpell` |
| Something that follows any spell being cast | Handle `CFSpellCastEvent`, raised on the caster once the spell is paid for, with the spell's action. Do not add another call to `CFSpellSystem.TrySpendCast` |
| A way of casting from spell slots (a class's, an archetype's) | A `CFCastingEntry` in `CFSpellbookComponent.Entries`: tradition, attribute, prepared or not, slots, repertoire. The class's is `class:<Id>` and is made first, so it is the main one. Find one with `CFCastingEntries` (`Main`, `Find`, `For`, `TryFor`, `EnsureMain` in tests), change them with `CFSpellbookSystem` (`AddEntry`, `RemoveEntry`, `SetSlots`, `Learn`, `AddToRepertoire`). A spell action names its entry in `CFSpellComponent.Entry` (`GrantSpell(mob, spell, entry)`): that entry's slots pay for it and its attribute sets the DC. `CFPreparedSpells` takes an entry. Never put slot data on the component itself |
| A second way of casting, from a feat | `!type:CFGrantSpellcasting` (`entry`, `tradition`, `ability`, `prepared`), `!type:CFGrantSpellSlots` (`entry`, `slots` from rank 1), a `Cantrip` choice with `entry`, and a `Spell` choice (`spellRank`, `entry`) for a ranked spell learned into it. `traditionByPick` makes either follow the option's `Named` pick, and `traditionSource` reads another feat's |
| A spell a prepared caster can prepare without a slot for it (a patron's spell) | `!type:CFGrantRepertoireSpell` (`spell`, `entry`). It gives no slot. It comes prepared once as it is learned, beyond the slots, so a new character can cast it before a first long rest; `startPrepared: false` turns that off |
| State that belongs to one class or one mechanic | A component of its own, given by a grant, never a field on the spellbook and never a check of the class id: `CFFocusPoolComponent` (Focus Points), `CFDivineFontComponent` (`!type:CFGrantDivineFont`), `CFBondedItemComponent`, `CFApparitionsComponent`, `CFSustainedSpellsComponent`, `CFWitchComponent`. `!type:CFGrantComponent` adds any component from YAML and leaves one already there alone |
| An archetype, or an archetype feat | An `archetype` in `Character/archetypes.yml` (`dedication`, and `class` for a multiclass one) and `cfFeat`s under `Feats/Archetype/<Name>/` with `archetype`, the `Dedication` trait on the first, and `requiresFeats` naming it on the rest. Text in `feats-archetype.ftl`. The Free Archetype slot (`cf.free_archetype`) is `CFLevelSlot.ArchetypeFeat` at levels 2 and 4, and `CFArchetypes.Fits` says what it takes |
| A feat of another class (Basic Maneuver, Basic Arcana) | A `Feat` choice with `featSlot: ClassFeat` and `featClass`. A feat that asks for a subclass option is left out |
| A grant that reads the pick of another option | `pickOf` on `!type:CFGrantChosen` (Arcane School Spell reads Wizard Dedication's school) |
| Hit Points given once | `flat` on `!type:CFGrantHitPoints` |
| What a Witch's familiar does when a hex is cast | `!type:CFGrantFamiliarGift` with a `gift` (`target`: `Ally`, `Enemy` or `Familiar`, `rangeFeet`, `effects`). `CFWitchSystem` runs it |
| A bonus against a kind of creature chosen on the wheel | `modeTraits` on `!type:CFBonusEffect`, one trait per `CFModeChoice` mode (Blood Ward) |
| A feat that changes what another option's reaction does | `!type:CFGrantChangeReaction` with the reaction's `name` and `addOnEnemy` or `replaceOnEnemy` (a Champion's cause feats). Each creature has its own copy of a reaction, so changing one is safe |
| A spell mode only some characters get | `requires` on the `CFModeChoice` mode (`CFModeRequirement`: `DirectedChannel`, `Cruelty`, `Mercy`), and `onlyMode` on `CFApplyConditionEffect` for what only that mode does. One mode on offer opens no wheel |
| Extra damage of another type on the user's next Strikes | `!type:CFInfuseStrikesEffect` (`dice`, `die`, `damageType`, `durationSeconds`), as Inner Upheaval. It shares Divine Infusion's fields on `CFCombatOptions` |
| A Sorcerer's blood magic | `!type:CFGrantBloodMagic` on the bloodline (`spells`, `onSelf`, `onTarget`, `sharesWithAlly`). `CFBloodMagicSystem` runs it when a bloodline spell is cast: on the first enemy reached, else on the caster. A feat that adds to it is a second grant. `CFBloodMagicSystem.Recent` and `needsBloodMagic` on `CFEffectAction` for what must follow it |
| An Oracle's curse, or a cursebound ability | `!type:CFGrantCurse` on the mystery (`perValue`, `atTwo`, `conditions`, `weaknesses`, `persistent`, `lessHealing`), and `cursebound: true` on a `CFEffectAction`. `CFCurseboundSystem.Raise`, `Lower`, `Clear`, `Value`. An effect action with a `CFAreaEffect` resolves the area around its user |
| A save inside an effect list that has no check of its own (a reaction's `onEnemy`) | `!type:CFSaveOrEffect` with `defense`, `failure` and `criticalFailure` lists. The DC is the user's class DC |
| A language from a class or a feat | `!type:CFGrantLanguage`. A `language` with `rarity: Rare` cannot be picked, as Wildsong |
| A spell that only works on some creatures | `targetTraits` on `CFTargeting` (Heal Animal: `Animal`) |
| Something that needs a morph or polymorph effect | `CFMorphs.IsMorphed`: a battle form or an animal Rage. `needsMorph`, `sameTarget` and `unarmedTypes` on a `CFStrikeAction`, `whileMorphed` on a `CFReaction` |
| A spell or action that puts items in the user's hand | `!type:CFSpawnEffect` with `at: User`, `toHand: true`, `count` and `heightenCount` (Cornucopia), and `onlyModes` to spawn something else per `CFModeChoice` mode (Spin Silk) |
| A subclass option (Racket, Instinct, Muse, ...) or a deity | A `cfClassChoice` or `cfDeity` prototype. Read a build's picks through `CFClassChoices`, not from `CFCharacterBuildData` directly |
| Spell / class / fixed DC and attack bonus | `CFCasting.Spellcasting`, `ClassDc`, `Fixed` (`Content.Shared.CF.Checks`). Cantrip rank: `CFCasting.CantripRank(level)` |
| Anything that targets, rolls a check, and applies effects (spells, bombs, traps, auras) | Put `CFTargeting`, `CFAreaEffect`, `CFCheck`, `CFDegreeEffects` (and `CFProjectileDelivery`, `CFModeChoice`, `CFHeighten`) on the source, then call `CFEffectSystem.DeliverToTarget` / `ResolveArea` / `ResolveTarget` (`Content.Shared.CF.Effects`). Do not write a new resolver. |
| Bonuses, fortune, action caps, resistances, persistent damage | `CFBonusSystem` (`AddBonus`, `AddPermanentBonus`, `Total`, `TryConsumeFortune`, `SetActionCap`, `AddResistance`, `AddPermanentResistance`, `ModifyDamage`, `AddPersistent`). A bonus can name a `trait` it counts against, or a `skill` |
| Give a condition | `CFConditionSystem.ApplyCondition(target, CFConditionKind, value, seconds, source, dc)` |
| Counteract a spell, or let one be counteracted | `CFCounteractSystem.TryDispel` and `Counteracts`. A reaction that counters a spell as it is cast is `trigger: EnemyCastsSpell` with `counterspellPrepared` or `counterspellSlot` (and a `trait`). A new lasting spell effect calls `CFCounteractSystem.Note` and files its bonuses under the key it returns, as `CFBonusEffect` and `CFApplyConditionEffect` do |
| Critical specialization | `!type:CFGrantCriticalSpecialization` with a `specialization` (groups, weapons, `minRank`, `when: Raging`, `TargetOffGuard` or `TargetIsPrey`, ...), or `criticalSpecializationLevel` on a `CFGrantWeaponFamiliarity`. `CFCriticalSpecializationSystem` has each group's effect. Do not add a flag to `CFCombatOptions` for it |
| Weapon stats for a Strike | `CFWeaponSystem.TryStats(weapon)` → `CFStrikeWeaponStats`; traits through `CFWeaponTraits` (never add weapon booleans: give the `cfTrait` a `rule`) |
| Worn armor, check penalty, Speed penalty, AC refresh | `CFArmorSystem` (`TryGetWornArmor`, `CheckPenalty`, `SpeedPenalty`, `RefreshArmorClass`) |
| Shields | `CFShieldSystem` (`TryGetRaisedShield`, `TryGetUsableShield`, `SetRaised`, `RaisedBonus`, `Block`). Raised is `CFShieldComponent.Raised` on the item. |
| Bulk and encumbrance | `CFBulk`, `CFEncumbranceSystem`; clumsy from `CFConditionSystem.Clumsy`. A weapon or shield worn on the belt, back or neck counts half (`CFEncumbranceSystem.IsHolstered`) |
| A new weapon or shield | Run `.agent/port-scripts/holsters.py` after adding it, so it can be worn on the belt, back and neck (shields: back and neck) with the right sprites. `CFHolsterTest` fails until you do |
| A group that fights together | An `encounter` prototype in `Resources/Prototypes/_CF/GOAP/encounters.yml`, placed with `CFEncounterSpawner`. Its tactics, goals and actions go onto each member's brain, and a stock mob it spawns gets one |
| A group that lives together: eats, farms, bakes, hunts animals, feeds its fire, stores food, tidies, and talks to anyone who can talk before it fights | An `encounter` with `tribe: true` (`Resources/Prototypes/_CF/GOAP/society.yml`), with its tools in `supplies`. `CFGOAPTribeSystem` holds what it knows, and a new chore is a `CFGOAPErrandStepSystem`. See `society.md` |
| Grinding something at a mortar | `CFMortar` on the mortar with a `grinds` map from a tag to the result (`Content.Shared.CF.Cooking`). Using the item on the mortar is a 2 second do-after, and the result lands in the same hand |
| An ingredient that becomes something else in water, such as flour into dough | `CFMixInto` on the ingredient (`reagent`, `amount`, `result`). Using it on a well or a bucket with enough in it does it at once |
| A fire that burns fuel and leaves ash | `CFFireplace` (`fuel`, `maxFuelLimit`, `ash`, `ashChance`) with a `storagebase` container for `CFFireplaceFuel` items. `CFFireplaceSystem.NeedsFuel`, `TryFeed` (lights it too), `IsBurning`. Each piece burnt spawns the ash beside it |
| Something that heat turns into another thing (dough into bread) | `CFTemperatureTransformation` with `entries`. `CFTemperatureTransformationSystem` swaps it in place, hand or store included. `SetCookedTemperature` sets off the change |
| A fire that heats what is set on it | `CFFireHeater` on the fire (the fireplace base has it). Each second it burns, things on its `ItemPlacer` gain `degreesPerSecond` up to `maxDegrees`, their liquids head for boiling, and each gets `CFHeatedEvent`. Stock `ChangeHeat` is in joules and leaves food lukewarm: do not use it for cooking. Its `ItemPlacer` takes items only, and the heater skips anything with `MobState`, so nobody standing in a fire is cooked. An overheated body cools in seconds (`CFBodyCoolingSystem`) |
| Setting food or a pot on a fire by clicking the fire with it | `CFCookingSurface` beside the fire's fuel `Storage` (the fireplace base has it). What the store refuses is set on top instead, and fuel still goes in. Without it the store claims every click and calls the dough too big. `CFCookingSurfaceSystem` |
| A mug, bottle or bucket that pours and fills | Stock `SolutionTransfer` with `canChangeTransferAmount`, as the ported mugs, goblets, bucket and vials have. Never `Injector` with `ignoreMobs`: it complains on every mob it is used on. `CFTapSystem` fills an empty one from anything it can draw from (a tap barrel, the well, a pot) before stock tries to pour it out |
| An item a storage must not swallow on click, so another interaction gets it (a plate or mug on a pot) | Handle `StorageInteractUsingAttemptEvent` on the storage's entity and cancel it for that item. CF added `User` and `Used` to the event (a marked edit). `CFSharedCookerSystem.OnStorageInteractAttempt` is the example |
| A dish cooked in a pot, pan or pie plate | A `cookingRecipe` in `Resources/Prototypes/_CF/Recipes/Cooking/` (`foodType`: `Meal`, `Soup` or `Pie`, `requirements` by ingredient tag or reagent, `foodData` for name and look). Nobody picks one: the cooker takes the hardest recipe its contents fit. `CFFoodCooker` cooks while heated, `CFFoodHolder` holds the dish, and a plate or bowl with `canAcceptFood` takes it. `CFSharedCookerSystem.GetRecipe` and `TryTransferFood` for code |
| An ingredient a dish can use | Tags on the item (`CFMeat`, `CFVegetable`, `CFSalad`, `CFDough`, ...). Vegetables and their slices come from `.agent/port-scripts/produce.py` |
| A potion, elixir or bomb | An entity in `Resources/Prototypes/_CF/Entities/Objects/Alchemy/` (`potions.yml`, `bombs.yml`) with `CFItem` (level, rarity: the Craft DC), `CFItemPrice` (the Archives of Nethys price) and `CFAlchemicalItem`. What drinking it does is a `CFDrinkEffects` list of the effect types spells use (`CFBonusEffect`, `CFApplyConditionEffect`, ...); healing stays `CFHealConsumable`. A bomb is a martial thrown `CFWeapon` with `Thrown20` and `Splash`, and a `CFBomb` for its splash, persistent damage and off-guard: it breaks on `CFStrikeResolvedEvent`, which every Strike raises on its weapon |
| Something an Alchemist makes on the spot | `!type:CFQuickAlchemyEffect` on an action with a `CFModeChoice`: `items` by mode, `vial: true` for versatile vials that scale with level. `CFQuickAlchemySystem.Make` puts it in the hand and makes it go inert. Versatile vials are the charges of `CFActQuickAlchemy` (`CFVersatileVials`, stock `LimitedCharges`): `CFQuickAlchemySystem.Vials`, `MaxVials`, `Refill`. A research field's vial is a mode with `requires` |
| Brewing a potion | A `craftingRecipe` with `tag: CFRecipeCauldron` and `category: Alchemy` in `Crafting/recipes_alchemy.yml`, naming each ingredient with `CFItemRequirement`, and a `CFFormula<Id>` in `Formulas/formulas_alchemy.yml`. The ingredients and 10 water go in the `CFCauldron`, it is set on a fire, and after `craftTime` the brewer (whoever last put something in) rolls Crafting against the item's DC: `CFCauldronSystem`. The ingredients cost about half the item's price (`CFAlchemyTest` checks). The Alchemy category needs the Alchemical Crafting feat for an `Alchemical` result and Magical Crafting for a `Magical` one (`CFWorkbenchSystem.BlockedReason`) |
| An alchemy ingredient | A plant item in `Objects/Alchemy/ingredients.yml` with the `CFAlchemicalHerbals` tag, its own tag, a `CFItemPrice` and its sap, picked from a `CFGatherable*` plant in `Structures/Flora/wild.yml` (`CFPlantGatherable` with `loot`, no growing). CP14's wild plants, as they were |
| Brewing a drink | `CFFermenter` on a barrel (`CFBaseBarrel` has it): `mashes` maps an ingredient's tag to a mash reagent, made from 10 water, and `ferments` maps the mash to the drink it turns into over time. `CFFermenterSystem.TryMash` and `Ferment` |
| Something an axe fells or a pick mines with no attack roll | `CFWorkable` on it (`kind`: `Chop` or `Mine`, `hits`, `sound`), and `CFWorkTool` with `kinds` on the tool (`Content.Shared.CF.Gathering`). `CFToolWorkSystem.TryWork` counts the swings, and `Does` asks whether a tool chops or mines. What it drops is its own `Destructible` threshold, as always |
| Breaking an object from code | `CFObjectBreakSystem.Break(user, target)`. Never deal one huge hit: stock stops at the first threshold in the list that deletes the entity, which on CP14's trees, rocks and veins is the overkill one that drops nothing |
| Soil a seed can go in | The `CFFloorDirtSeedbed` tile a fork digs, or anything with `CFSoil`, such as the buildable `CFSeedbed`. `CFFarmingSystem.CanPlant` checks both |
| A monster's AI | Every CF monster thinks with GOAP: `CFBaseMonster`, which every monster has as a parent, has `CFGOAPBrain`. Set `CFGOAP.profile` to a `cfGoapProfile` and `CFGOAP.tactics` to a `goapTactics`. A leader that fights unlike its group sets `keepOwnLists: true`. Stock SS14 mobs keep stock HTN |
| A firearm that misfires, and what a Gunslinger does with a gun | `CFGunslingerSystem.Jam`, `TryClear`, `IsJammed` (`Jammed` on `CFRangedWeapon`; only a firearm jams, and 1 action clears it). `reloadsFirst`, `misfires`, `usesBomb` and `twoWeapons` on a ranged `CFStrikeAction`. An action with a gun that is not a Strike is a `CFGunAction` (`Actions/gunslinger.yml`). What a way does as a fight begins is `!type:CFGrantInitialDeed`. A penalty to ranged attack rolls only is `stat: RangedAttackRoll` |
| Loading a firearm or crossbow | `CFReloadSystem.TryReload` (`free: true` when it comes inside another action, otherwise it costs the weapon's `Reload` in actions). A shot itself always costs 1. A weapon with reload 0 (a bow) is nocked for free 0.1 seconds after each shot (`ScheduleNock`, also called after a Strike action takes its arrow); one with a reload is loaded with use in hand (Z), the Reload alternative verb (Alt+Z) or by clicking it with a round, and stock's own insert with a user is refused for it. A monster with `CFArrowSupply` still nocks at once and pays the reload with the shot. A one-handed one needs the other hand empty or holding the round, unless `needsHand: false`. A new weapon or ammunition for sale in the lobby is a `loadout` in `Loadouts/cf_loadouts.yml`, listed in `CFWeaponsMelee`, and the item needs a `CFItemPrice` |
| A stance or a flourish | A stance is an action parented on `CFActStanceBase` with a `CFStance` (`Resources/Prototypes/_CF/Actions/stances.yml`). Its `bonuses` can name a `skill`. Entering one raises `CFStanceEnteredEvent` on the creature, and a bonus added under `CFStanceSystem.BonusSource` ends with the stance (`CFMagusSystem`). A flourish is any action with `CFFlourish`. Grant either with `CFGrantAction` |
| A spell or action with options: its action count, a mode, an energy | A `CFModeChoice` on the action with one `modes` entry each. The action wheel asks before it is used. A mode can set `actions`, `rangeFeet`, `touch`, `areaShape` and `areaFeet`, `sizeFeet` (the source's own area in this mode), `damageType` and `requires`. See Heal (`Spells/1/CFHeal.yml`), Earthworks and Resist Energy. Anything that sizes an area asks `CFSpellshapeSystem.AreaFeet` |
| Healing that is vitality or void, and hurts the other side | `!type:CFVitalEnergyEffect` with `energy`, and `harmedBy` on `CFCheck` so only those it hurts roll. `CFVitalEnergies.Heals` and `Harms` say which creatures |
| A deity's domain, and its domain spell | A `cfDomain` in `Character/domains.yml` with `grants` (`CFGrantFocusSpell`, or for a reaction spell `CFGrantFocusPoints` and a `CFGrantReaction` with `focusPoints`), listed in a `cfDeity`'s `domains`. An option picks one with `kind: Domain` in `choices` and gives it with `!type:CFGrantDomainSpell` |
| An option where the player picks a cantrip or skill | A `choices` list on the `cfFeat`, `cfHeritage` or `cfClassChoice`. Read answers through `CFOptionChoices`, not `CFBuild.OptionPicks` directly |
| A pick the player can change each day | `daily: true` on the `choices` entry. The sheet's Daily tab plans it, and `CFDailyChoiceSystem.Apply` swaps it in at a long rest. A new kind of pick needs a line in its `TakeBack` |
| A bonus that only counts while raging, with panache, or unarmored | `!type:CFGrantWhile`, run by `CFWhileBonusSystem` |
| What a Barbarian instinct or feat does to Rage | `!type:CFGrantRage` (`damage`, `attackDie`, `attackType`, `damageType` for damage of its own type, `casterDamage`, `oversizedDamage`, `heals`, `darkvision`, `scent`, `keenSenses`, `bulk`). An action with the rage trait sets `needsRaging` on `CFEffectAction` |
| A weapon built for a larger creature | `oversized: true` on `!type:CFGrantItem` gives it `CFOversizedWeapon`: whoever holds it is clumsy 1 |
| An aura, or something an aura does | `!type:CFGrantAura` with a list of `effects`. `CFAuraSystem` runs them. Do not add a physics sensor for one. An aura is a circle of `CFAuraSystem.Radius` around where its owner stands, not tiles, and the client draws that same circle. An effect can set its own `sizeFeet` and `includeSelf` |
| Taunting an enemy | An action with `CFTauntAction` (`Resources/Prototypes/_CF/Actions/taunts.yml`), or `tauntsTarget: true` on a `CFStrikeAction`. `CFTauntSystem` runs it |
| A weapon whose damage type can be switched | `CFDamageMode` with a `types` list. Use in hand cycles it for 1 action, and the hand status shows it. `CFWeaponSystem.TryStats` reads it |
| Something a Thaumaturge needs in hand | `CFImplement` on the item, `CFImplementSystem.IsHolding`, and `CFNeedsImplement` on an action |
| Amping a psi cantrip | `CFPsiCantrip` on the spell's action, with what the amp changes. `CFPsiSystem` spends the Focus Point |
| An amp a feat gives in place of the cantrip's own (Mental Balm, Homing Beacon) | A spellshape action with `amp: true` and an `ampVariant` (`CFAmpVariant`), granted with `CFGrantAction`. `CFPsiSystem.ApplyFeatAmp` runs it after the cantrip's effects, and the cantrip's own amp numbers do not apply. A beaconed creature cannot be concealed: `CFPsiSystem.IsBeaconed` |
| A Psychic flag (the Oscillating Wave's energy, Psychic Rapport) | `!type:CFGrantPsychicOption` with `option`, on `CFPsychicComponent`. The energy a cast deals instead of its own is `DamageTypeOverride` on `CFEffectArgs`, from `CFPsiSystem.EnergyOverride` |
| A lock on a creature that goes off when it Strikes or casts (Forbidden Thought) | `CFPsiSystem.Lock` and `CheckLock`, called from `CFStrikeSystem.PerformStrike` and `CFPsiSystem.NoteCast`. `!type:CFForbiddenThoughtEffect` reads the mode |
| An effect that only runs for some modes of a `CFModeChoice` | `onlyModes` on `CFDamageEffect`, `CFForcedMovementEffect` and `CFApplyConditionEffect` (Kinetic Ram). `CFEffectArgs.Mode` and `ModeFits` for a new effect |
| A psyche action that has to follow Unleash Psyche at once | `withinSeconds` on `CFNeedsUnleashed` (Violent Unleash) |
| A Commander's tactic | An action with `CFTacticAction` in `Resources/Prototypes/_CF/Actions/tactics.yml`, and a `cfClassChoice` entry per tactic slot. `CFTacticSystem.Squad` says who answers |
| What a tactic does | `squadEffects` on every member, `targetEffects` on the member it is aimed at, or a flag: `raisesShields`, `reloads`, `easesFrightened`, `offGuardAdjacent`, `targetStrikes`, `needsSquadAdjacent`, `doubleTeam`, `repositions`, `swapsPositions`, `endIt`. A planted banner is `CFPlantedBanner`, and `CFNeedsBanner` makes any action need one |
| A Lore the character knows | `!type:CFGrantLore` with `lore`. Lore is one skill: the name is what differs |
| A chosen action from the second pick of an option | `slot` on `!type:CFGrantChosenAction`, and the pick's `pick:` prefix is dropped for the lookup |
| A bonus for the next other creature to attack a target (Guiding Shot) | `!type:CFGuideEffect`, `CFConditionSystem.SetGuidance` and `TakeGuidance` |
| Something whose spells and ranged attacks set off no reactions for a while | `!type:CFScreenEffect`, `CFConditionSystem.IsScreened` |
| A reaction that trades places with the ally it saves | `swapsPlaces` on an `InterceptsDamage` reaction |
| A climb Speed for a while | `!type:CFClimbSpeedEffect`, `ClimbSpeedUntil` on `CFCombatOptions` |
| An aura that only works in a stance, with a banner or in medium or heavy armor | `needs` on the aura effect: `Stance` (with `stance`), `HasBanner`, `MediumOrHeavyArmor` |
| A reaction Strike that slows, or only in a stance | `slowsOnHit` and `whileStance` on an `EnemyLeftReach` reaction with `strikes` (Not So Fast) |
| A reaction that rushes its owner to the ally it saves | `follows: true` on an `InterceptsDamage` reaction (Intercept Attack) |
| An effect action that rushes at its target first, or raises the shield as it goes | `closesFeet` and `raisesShield` on `CFEffectAction` (Flying Tackle, Shielded Attrition) |
| A Trip whose success is a critical success | `successIsCritical` on `!type:CFTripEffect` |
| A save upgrade that only counts while the shield is raised | `whileShieldRaised` on `!type:CFGrantSaveUpgrade` (Shield Your Eyes) |
| Making an enemy spend its reaction | `!type:CFSpendEnemyReactionsEffect` with `feet` |
| An ally a Guardian has sworn to protect | `CFCombatOptions.Charge`, set by the Swear to protect verb (`CFTauntSystem.SwearToProtect`), and `Bodyguard` for the stronger Taunt |
| Something that needs an Inventor's innovation | `CFInnovation` on the item or construct, `CFInventorSystem.IsUsing`, and `unstable: true` on a `CFStrikeAction` |
| An Inventor's weapon innovation, or its construct's modification | `!type:CFGrantInnovationWeapon` on the modification (`traits`, `modes`, `dieStep`, `twoHand`, `traitPicks`) with a `Named` choice whose options are weapon ids; `CFInventorSystem.MakeWeapon` builds it, and `CFInventorComponent` on the Inventor remembers it. `!type:CFGrantConstructModification` (`speedFeet`, `darkvision`, `skills`), applied by `ApplyConstructModifications` when the construct spawns. A flag such as Built-In Tools or Reverse Engineer is `!type:CFGrantInventorOption`. `CoreType` is what the innovation explodes with, and `innovationCore: true` on a `CFDamageEffect` deals it |
| A subclass option that only fits beside another (an armor modification and the armor innovation) | `requiresChoice` on the `cfClassChoice`. `CFClassChoices.Selected` drops one whose requirement is missing, and the builder hides it |
| A weapon trait that does something on a hit | A `rule` on the `cfTrait`, a field on `CFWeaponTraits` read in `From`, and the effect in `CFStrikeSystem` where the damage lands (Hampering, Razing, Tearing). Never a weapon boolean |
| An effect action that needs a free hand, or works on the foe the user has grabbed | `needsFreeHand`, `needsGrabbedFoe` on `CFEffectAction` (Tamper, Oil Fire). `CFConditionSystem.Grabbing` is who the user holds, and `!type:CFReleaseGrabEffect` lets go |
| An effect action that cannot be used in heavy armor or while encumbered | `needsLightLoad` on `CFEffectAction` (Swift Flutter) |
| A bonus to one skill action only, not the whole skill | A `CFBonusStat` of its own (`TumbleThrough`), passed as `also` to `CFConditionSystem.RollSkill` and `SkillBonus` where that action rolls |
| Wind that puts out small fires and blows gas away | `!type:CFGustEffect` (`feet`). `CFGustSystem` on the server puts out burning things that are not hearths, ends persistent fire on creatures, and calls `CFBreathGasSystem.Disperse` and removes smoke |
| What an ancestry can eat | A stomach organ of its own in the species' `InitialBody`, with stock `specialDigestible` tags (exclusive by default), and food with `requiresSpecialDigestion: true` on `Edible` that only that stomach takes (Mothfolk and `CFCotton`). A feat that widens the diet swaps the organ with `!type:CFGrantOrgan`: `StomachComponent` is access-restricted and not networked, and nothing in stock can refuse a meal from outside |
| An ancestry whose own body is not the humanoid one | `bodyName`, `bodyDescription` and `bodyParts` on `cfAncestry`: the sprite picker's name, text and licence for the default body (Mothfolk on the stock moth) |
| A Strike action with the weapon innovation, or made together with the construct | `innovationWeapon`, `withConstruct` on `CFStrikeAction` (Wukong Extension, Duo Dragon Kick) |
| Persistent damage that grows with level | `persistentFlatPerLevel` on `CFDamageEffect`: 0.5 is half the level, at least 1 |
| A creature a spell or ability calls | `CFSummoned` on it: Summoned trait, a puff of smoke and no body when it dies or is sent away (`CFSummonedSystem.Unsummon`). Bind it with `CFCompanionSystem.Bind` |
| A spell that summons a creature | `!type:CFSummonEffect` with a `creatures` list by rank (`Spells/1/CFSummonAnimal.yml`). Each creature is an entity in `Entities/Mobs/summons.yml` with its monster as first parent and `CFSummonedCreature` second. A feat that lets a prepared caster cast a spell in place of a prepared one is `!type:CFGrantSwapSpell` |
| Something a pet wears (a collar, saddlebags) | The `CFPet` inventory template (`InventoryTemplates/pet.yml`, neck and back), which `CFCompanionBase` gives. A pet on a stock body that has an inventory of its own sets `templateId: CFPet` itself, or the stock one wins: `CFPetGearTest` fails. The item needs the `CFPetWearable` tag. `CFCharacterSpawnSystem.WearPetGear` puts chosen gear on, and `CFSaddlebagsSystem` lets anyone who could not harm the pet open its bags |
| A familiar, or any companion that must not fight | `peaceful: true` on its `CFCompanion`, as `CFFamiliarBody` has (`Companions/familiars.yml`). A new familiar is a `cfPet` with `kind: Familiar` and an `entity` parented on a stock body and `CFFamiliarBody` |
| A companion's AI | It is a GOAP brain from `CFCompanionBase`. Steer it with `CFCompanionSystem.OrderAttack` (goes for that one first), `ComeAlong` and `StopOrder`. Do not drive it with `NPCMeleeCombat` |
| A Summoner's eidolon | `Choices/summoner.yml` with `!type:CFGrantEidolon`. `CFOnEidolonEffect` runs effects on the manifested eidolon. An eidolon ability the Summoner orders is an action with `CFEidolonStrikeAction` (`ranged`, `rangeFeet`, `closesFeet`, `bonusIfRushed`), or `CFEffectAction` |
| What an eidolon type or evolution feat changes about the eidolon | `!type:CFGrantEidolonBuild` (`versatile`, `senses`, `bloodlettingClaws`, `reactiveDismissal`, `strikesBack`, `spiritTouch`, `spiritAgainst`, `traits`, `saveBonusTraits`, `resistances`), applied when it manifests. An energy the player picks is `!type:CFGrantEidolonEnergy` with `use`. What a hit of its adds is in `CFEidolonSystem.NoteHit`; the manifested body carries `CFEidolonBody` |
| Fast healing | `!type:CFFastHealingEffect` (`amount`, `heightenAmount`, `durationSeconds`), kept on `CFFastHealingComponent` and pulsed every 6 seconds |
| A reaction where a companion Strikes for its owner, or a creature Strikes back when hurt | `eidolonStrikes` or `strikes` on a `Damaged` reaction (Dutiful Retaliation, Surprising Anatomy). `resistDoubleLevel` and `dismisses` on a `WouldBeDamaged` one (Reactive Dismissal) |
| A rune that goes on an item at a workbench | A `craftingRecipe` with `attachRune: true`, a `CFRuneItem` on its result and a `CFRuneTargetRequirement` (`count: 0`) in `Crafting/rune_recipes.yml`. `CFRuneSystem.CanAttach` says what can hold it |
| A Runesmith rune | A `cfRune` in `Combat/runes.yml` and a `CFActTrace` action in `Actions/runes.yml`. The action's `CFCheck` and `CFDegreeEffects` are what invoking it does. With a `CFAreaEffect` on it the invocation reaches around the bearer (Baruiel, Pluuna) |
| A feat that traces or invokes runes inside another action | `!type:CFTraceRuneEffect` with `runes` (one per `CFModeChoice` mode, `onShield` for the shield in hand), `!type:CFInvokeRunesEffect`, `!type:CFInvokeAllEffect`, `!type:CFTransposeRuneEffect`. A Demoralize inside an action is `!type:CFDemoralizeEffect` |
| What a Runesmith's feats change about its runes | `!type:CFGrantRunesmithOption` (`RuneSinger`, `SmithingWeapons`) on `CFRunesmithComponent`; a tattooed rune is `!type:CFGrantRunicTattoo`, restored by a long rest through `CFRuneSystem.RestoreTattoo` |
| Calling a creature to the user's side | `!type:CFTeleportToUserEffect`: an ally at once, an enemy on a failed save (Zohk) |
| An Exemplar's ikon | A `cfIkon` in `Combat/ikons.yml`, a `CFActShift` action and a `CFActTrans` action with `CFIkonTranscendence` in `Actions/ikons.yml`, and `!type:CFGrantIkon` on a `cfClassChoice` |
| A transcendence a feat gives, for any ikon of a kind | `anyIkon`, `anyWeapon` or `anyMelee` on `CFIkonTranscendence` in place of `ikon` (Steel on Steel, Through the Needle's Eye, Follow the Threads of Fate) |
| What happens after an Exemplar's transcendence | A `CFEpithet` case in `CFIkonSystem.RunEpithet`, given with `!type:CFGrantEpithet`. A feat that changes the ikons is a `CFExemplarOption` with `!type:CFGrantExemplarOption`, and the spark's energy is `!type:CFGrantSparkType` from a `DamageType` pick |
| Marking one enemy for extra damage on every hit | `!type:CFMarkEffect` (`damage`, `damageDie`, `durationSeconds`), on `CFCombatOptions.MarkedTarget` (Vow of Mortal Defiance) |
| Healing a creature cannot receive, or receives halved | `CFConditionKind.HealingBlocked`, and `HealingHalved` at 2 for void as well as vitality. `CFEffectSystem.Heal` reads both |
| Stowing what is held and drawing worn weapons in one go | `!type:CFLightningSwapEffect` |
| An action with a target its `CFTargeting` must allow | `CFEffectActionSystem.OnTarget` asks `CFEffectSystem.CanTarget`, so `targetTraits` holds for effect actions too |
| An Animist's apparition, or a spell that is sustained | A `cfClassChoice` pair in `Choices/apparitions.yml` with `!type:CFGrantApparition`. `sustained: true` on `CFSpell` makes any spell sustained: it runs its effects again every 6 seconds for a minute with no input, and only Dispel Magic ends it sooner (`CFSustain`, `CFSpellSystem.IsSustaining`). Never make a player re-use an action to keep a spell going |
| A grave spell, or anything a Necromancer casts through a thrall | A spell in `Spells/Focus/focus.yml` with a whitelist of `CFThrall` and a `CFThrallBlastEffect`. `filter: Allies`, `includesUser` and `noCheck` for one that helps (Muscle Barrier). `CFThrallSystem.Nearest` finds the user's thrall nearest a point |
| What a Necromancer's thralls are like | `!type:CFGrantThralls` (`extra`, `bloodReturns`, `extraSpeed`, `damageType`, `teamwork`, `climb`, `trait`, `spiritDamage`, `leavesTerrain`) on `CFNecromancerComponent`. `CFThrallServerSystem.OnCreate` reads it when they rise |
| An action that needs a thrall near, or every Focus Point spent | `needsThrallFeet` and `needsNoFocus` on `CFEffectAction` (Consume Thrall). A reaction that needs or spends a thrall beside its owner is `needsThrallAdjacent` and `destroysThrall` (Body Shield), and one that raises a thrall where an enemy died is `createsThrall` on `CreatureDied` (Inevitable Return) |
| A Strike that counts as two attacks for the multiple attack penalty | `countsAsTwo` on `CFStrikeAction` (Draining Strike) |
| Heal or Harm that never heals an enemy, or heals the wrong side | `MasteryOfLifeAndDeath` and `InvertHarm` on `CFCombatOptions`, read by `CFVitalEnergies.HealsFor` and `HarmsFor`. Use those, not `Heals` and `Harms`, wherever a caster is known |
| A reaction to damage of one type from anywhere, with temporary Hit Points after | `damageTypes`, `anyDistance` and `tempHpLevel` on a `WouldBeDamaged` reaction (Void Siphon) |
| A spellshape that reads what the spell dealt | `CFSpellshapeSystem.NoteDamage`, which `CFDamageEffect` and `CFVitalEnergyEffect` call after `DealDamage` (Vampiric Spell) |
| A grant that must run while a deleted entity still has its place | Handle `EntityTerminatingEvent`, not `ComponentShutdown`: the entity is detached to nullspace before its components shut down (`CFThrallSystem.OnTerminating`) |
| A skill trained for a while by a spell | `!type:CFTemporarySkillEffect` (`skills`, `expertRank`, `masterRank`, `durationSeconds`), kept on `CFCombatant.TemporarySkills` (Traveling Workshop) |
| A stance that adds a spell's rank to its damage and healing | `channeler: true` on `CFStance`, read by `CFEffectSystem.PotencyBonus` for apparition and vessel spells. Something that follows a cast from a slot in it is `CFAnimistSystem.NoteCast` |
| A keener sense that only finds some creatures | `traits` on `!type:CFGrantSeek` (Apparition Sense: Undead and Spirit). `CFSeekSenses.Covers` says whether it works on a creature |
| An Animist's vessel spell, or a spell an apparition teaches | `vessel` and `spells` on `!type:CFGrantApparition`. A feat that adds a spell to the apparition repertoire uses the same grant with `spells` alone (Walk the Wilds) |
| An action where the user rolls a skill against a creature's defense DC (Goblin Song, Catfolk Dance) | `CFCheck` with `defense` and `skill`. The degree is the user's, so put the result in `success` and `criticalSuccess` |
| An action that Demoralizes or Feints at its own range | A `CFActivityTarget` action with `CFActivity` `kind: Demoralize` or `Feint` and a `TargetAction` range |
| One of several actions, by what the player picked for the option | `!type:CFGrantChosenAction` with an `actions` map from pick values to action ids, beside a `choices` entry |
| An action that only applies effects | An action parented on `CFActivityInstant` or `CFActivityTarget` with `CFEffectAction` and `CFDegreeEffects` (`Resources/Prototypes/_CF/Actions/effects.yml`). Grant it with `CFGrantAction`. `unstable: true` makes it an Inventor's unstable action |
| A Swashbuckler finisher | A Strike action with `finisher: true` on its `CFStrikeAction`, and `wheel: false` on its `CFRadialSlot`. It needs panache and spends it. Finishers live on the weapon: Z on the held weapon switches to the next one its holder knows and Alt+Z performs it (`CFFinisherSystem`), so a new finisher needs nothing more than its action |
| A focus spell that is a Strike (a Magus's conflux spell) | A `CFStrikeAction` with `focusPoints: 1`, and `rechargesSpellstrike: true` for a conflux spell. Give the Focus Point with `CFGrantFocusPoints` |
| An action that is a Strike with something extra | An action parented on `CFActStrikeBase` with a `CFStrikeAction` (`Resources/Prototypes/_CF/Actions/strikes.yml`). Say what it needs (`press`, `twoHandedWeapon`, `needsFreeHand`, `groups`, ...) and put effects in `onHit`, `onCritical` and `onFailure`. A Shove is `!type:CFForcedMovementEffect`, a grab `!type:CFGrabEffect`, a Trip `!type:CFTripEffect` |
| A spell that turns the caster into something else (a battle form, a polymorph) | `CFBattleFormSpell` on the spell's action, with a `CFModeChoice` mode per form (`Spells/2/CFAnimalForm.yml`). Every form needs a `sprite`: the client draws it in place of the body (`CFBattleFormVisualsSystem`), and the HUD shows the spell and shape, as "Animal Form: Cat". `CFBattleFormVisualsTest` fails a form without one. `tiers` are its numbers at higher ranks, and a form can set `minRank`, `noStrikes`, `durationSeconds` and `physicalWeakness`. `CFBattleFormSystem` gives the Dismiss Form action |
| A focus spell | An action in `Resources/Prototypes/_CF/Spells/Focus/focus.yml` with `focus: true` on its `CFSpell` and rank 0, and a `cfSpell` with no traditions. Grant it with `CFGrantFocusSpell` |
| A spellshape | An action parented on `CFActSpellshapeBase` with a `CFSpellshape` (`Resources/Prototypes/_CF/Actions/spellshapes.yml`). Grant it with `CFGrantAction`. It is a lasting toggle (the user's choice, 8 December 2026): turning it on is free, it stays on until it is turned off or another is turned on, and every spell cast while it is on costs 1 more action (`CFSpellshapeSystem.Surcharge`, added by `CFActionPoolSystem.ActionCount(action, user)`; 0 for one in the `Free` group, as Amp). `once: true` turns it off after one spell (Grasping Spirits Spell). It is not on the wheel, the deck's lists or the hotbar: the HUD's Spells tab gives every spellshape a character has a toggle button (`CFSpellshapeRow`), named as the action without a trailing " Spell". Off is `CFSpellshapeSystem.TurnOff` |
| Something that happens as a fight begins (the rules' "roll initiative") | Handle `CFFightStartedEvent`, which `CFFightSystem` raises on a creature at the first attack it makes or takes after 30 seconds without one |
| Confused, controlled, fleeing, restrained, slowed or quickened | `ApplyCondition` with that `CFConditionKind`: all six are kept in `CFConditionComponent.Values`. Slowed and quickened set the action pool through `CFConditionSystem.RefreshMaxActions`: never call `SetMaxActions` yourself. `CannotActHostile` and `CannotCast` say what restrained and fleeing stop. Who a controlled creature fights for is `CFFactionSystem.Side`, which `CanHarm` and `GetAlliance` already read, and a confused creature can harm anyone. A player keeps the body in all of them (decided 24 November 2026) |
| A poison or a disease | A `cfAffliction` with the `Poison` or `Disease` trait (`Afflictions/monsters.yml`): `seconds` per stage for one in rounds, `worldMinutes` for hours and days, `maxSeconds`. Give it with `!type:CFExposeAfflictionEffect`, on a monster's bite through `CFStrikeRider`. `CFAfflictionSystem.Has` and `Cure` (`!type:CFCureAfflictionEffect`). The Poisoned and Diseased conditions are its markers: do not apply them yourself |
| A monster with several Strikes, Grab, Knockdown, Push, resistance to all damage, fast healing, a condition by nature, or an elite or weak version | Data on the monster: `CFMonsterAttacks`, `CFResistances` with `all`, `CFFastHealing`, `CFInnateConditions`, `CFAdjustment` (`Content.Shared/_CF/Combat/`). The rows are in `importcreatures.md`. `CFMonsterAttackSystem` picks the attack and runs follow-ups through `CFManeuverSystem.FollowUp`. Do not add a monster-specific system for one of these |
| A monster's ranged attack, or one that deals no damage | An action parented on `CFActMonsterShotBase` (`Actions/monster_shots.yml`): the effect pipeline's `CFTargeting`, `CFCheck` and `CFDegreeEffects` on an action marked `CFMonsterShot`. `CFMonsterShotSystem.TryGetReady`, `Worthwhile` and `TryShoot` for code with no player. Holding a creature in place until it Escapes is `!type:CFStickEffect`, which leaves a `CFStickyHold` entity on it, and holding it on a leash is `!type:CFTetherEffect` (`CFTethered` on the creature); `CFConditionSystem.ReleaseGrab` ends both. A monster Strike's reach is per attack: `CFMonsterAttackSystem.ReachFeet`, and `PickFor(monster, target)` is how the AI says who it is fighting |
| What a creature is immune to | `CFConditionImmunity`: `conditions`, `traits` (effects with the trait do nothing), `criticalHits`, `precision`. `CFConditionSystem.IsImmune`, `IsImmuneToTraits`, `ImmuneToCriticalHits`, `ImmuneToPrecision`. Immunity to a damage type stays a `CFResistances` entry of 9999 |
| A condition | `CFConditionSystem.ApplyCondition` with a `CFConditionKind`. Enfeebled, drained, doomed, dazzled, fatigued, deafened and fascinated are read with `CFConditionSystem.Value`. Stunned takes actions at once |
| An action or reaction that moves its user | `closesFeet` or `stepsBackFeet` on a `CFStrikeAction`, `follows: true` on a `CFReaction`, `!type:CFLeapEffect`, and `!type:CFFreeStepEffect` for leaving reach without cost |
| A skill action reached by right-click (Steal, Perform, Subsist, Track, Cover Tracks, Treat Poison, Treat Disease, Repair) | A verb in `Content.Server/_CF/Actions/CFSkillActionSystem.cs`, on `GetVerbsEvent<InteractionVerb>`: `CFCombatant` and `CFShield` are the two it listens on, and `Verb`, `AlternativeVerb` and `ExamineVerb` on `CFCombatant` are already taken by other systems. A feat that changes one is a `CFCombatOption` flag read there (`Pickpocket`, `Forager`, `QuickRepair`) |
| The multiple attack penalty on a check with the attack trait that is not a Strike | `map` on `CFConditionSystem.RollSkill` (`CFAttackMap`: `Count`, `WithStrike`, `AfterStrike`, `None`), read through `CFActionPoolSystem.TakeAttackMap`. `attackMap` on `!type:CFTripEffect` |
| Trip, High Jump or Long Jump from code | `CFManeuverSystem.CanUse` and `TryUse` with `CFBasicAction.Trip`, `HighJump`, `LongJump`. `!type:CFTripEffect` inside an effect list |
| A general or skill feat that should work | An entry in `WORKING` in `.agent/port-scripts/general_feats.py`, and what it does here in `NOTES`, then run the script. Never edit `Feats/General/feats.yml` or `feats-general.ftl` by hand |
| A reaction | A `CFGrantReaction` with a `CFReaction` (trigger, requirements, what it does). `CFReactionSystem` runs it and spends the creature's one reaction. Add a trigger there rather than a new flag on `CFCombatOptionsComponent`. Its place in the order comes from the level of what granted it (`CFCharacterFeatureSystem.SourceLevel`). A feat that improves another feat's reaction uses `!type:CFGrantWidenReaction` with the reaction's `name` |
| A reroll or a bonus on a failed skill check | A reaction on `SkillCheckWouldFail` (`rerolls`, `resultOfProficiency`, `criticalFailureIsFailure`, `skills`, `needsTrained`), or `andSkillChecks` on a `SaveWouldFail` one. Skill rolls go through `CFReactionSystem.AnswerSkillCheck` |
| A misfortune effect: the next attack roll or skill check rolled twice, taking the lower | `!type:CFMisfortuneEffect` (`durationSeconds`, `lasts` for every roll until it ends) (Ill Omen). `CFBonusSystem.GrantMisfortune`, `TryConsumeMisfortune`, and `RollWithFortune`, which every attack roll and skill check goes through: fortune and misfortune cancel each other |
| Unarmed Strikes as if they had weapon runes (Runic Body) | A bonus to `UnarmedPotency` (item, the potency) and `UnarmedDice` (the striking dice). `CFStrikeSystem` takes the higher of these and the fist's own for an unarmed Strike |
| A premade hero, and a new player's first character | A `premadeHero` in `Character/premade_heroes.yml` with its text in `premade-heroes.ftl`, added to `CFPremadeHeroTest.Iconics`, which checks validation keeps every pick, and `CFPremadeHeroSpawnTest`, which spawns it. A comment above a hero says where it differs from its sheet. A player with no saved character gets a random one (`CFNewAccountProfile`) |
| Actions for code with no player | `CFManeuverSystem.CanUse` and `TryUse` with a `CFBasicAction`, `CFStrikeSystem.TryFeatStrike` |
| A Feint, or anything off-guard only to one creature's melee attacks | `CFConditionSystem.ApplyFeint`, and `IsOffGuardTo(target, attacker, melee)`. A Feint good for one attack is used up by `NoteAttackRoll`, which Strikes and spell attacks call. A penalty to attacks against one creature is `Overextend`, read through `CircumstanceAttackPenalty` with prone |
| Whether two creatures are next to each other (a touch, tracing a rune for 1 action) | `CFEffectSystem.Adjacent`: edge to edge, as a melee swing measures, within `AdjacentFeet` (6). Never a centre to centre distance of your own: a creature diagonally beside the user, or one that just stepped, came out too far. `CFEffectSystem.InRange` uses it for touch |
| Cover between two creatures, or from where an area starts | `CFCoverSystem.Cover` → `CFCover` (`Content.Shared.CF.Cover`), and `AcBonus`, `ReflexBonus`, `StealthBonus`, which already leave out what a raised shield or another circumstance bonus gives. `TookCover`, `TryTakeCover`, `EndCover` for Take Cover. An area resolver passes its origin to `CFEffectSystem.ResolveTarget` as `areaOrigin` for the Reflex bonus. Do not cast your own sight lines |
| How bright it is somewhere, and what that does to sight | `CFLightSystem.LevelAt` → `CFLightLevel`, and `Obscured(target, observer)` → `CFObscured` (`Content.Shared.CF.Lighting`; not `CF.Light`, which would shadow stock's namespace). `PassFlatCheck`, the Strike's unseen attacker and Hide already read it. A new monster needs its printed senses on `CFSenses`, or it is blind in a cave. A body that sheds light is `!type:CFGrantLight` (`radiusFeet`, `dimOnly`). A test that needs darkness turns `cf.light_rules` on and darkens the map as `CFLightTest.Darken` does |
| Whether a character knows what a magic item is | `CFIdentifySystem.Knows` and `Believed` (by kind: the prototype and its runes, `KindOf`). An examine line that would give an item away (its healing, runes, striking dice) asks `Knows` first. A new magic item needs the `CFMagical` tag or the `Magical` trait, and a `CFItem` with its rarity: a common one keeps its description |
| Whether a creature can see another | `CFStealthSystem.Detection`, `IsUnseenBy`, `Reveal`. Spending actions reveals a creature unless `TrySpendActions` is told `stealthy` |
| Traps and hazards | `CFHazard` (Stealth DC, detect radius, trigger size, disarm checks) plus `CFCheck` and `CFDegreeEffects` for what it does. `CFHazardSystem` handles noticing, triggering, and disarming. A `CFFaction` on the hazard protects its allies. Disabling it raises `CFHazardDisarmedEvent`; `CFExperienceSystem.AwardHazard` gives the disarmer's company XP for the hazard's `level` (simple or `complex`). See `Resources/Prototypes/_CF/Entities/Hazards/traps.yml`. |
| A breath weapon, or another area a creature uses and then has to recharge | An action parented on `CFActBreathBase` (`Resources/Prototypes/_CF/Actions/breath.yml`). `CFBreathWeaponSystem.TryBreathe` for code with no player. The rolled recharge is the action's cooldown. `CFBreathGas` on the action makes it a gas cloud that spreads over the area like atmos, stops at walls, and makes anyone on a filled tile roll once (`CFBreathGasSystem`). `CFAreaFill` with a `reagent` and `rolls: WhenFilled` makes it pour out as liquid instead, with the save when it has filled. `CFEffectSystem.CreaturesInTiles` and `ResolveTiles` work on a set of tiles |
| An area that can be seen: flames, sparks, puddles, a splash | `CFAreaFill` on the source, beside `CFAreaEffect`: a `tile` effect from `Entities/area_fills.yml`, or a `reagent` for puddles. `lingerSeconds` keeps it, and whoever moves faster than a walk on it rolls again (Grease). `CFEffectSystem.ResolveArea` hands over to `CFAreaFillSystem`, so spells, breaths, bombs and traps all get it. It stops at walls, and only creatures on tiles it reaches roll. For something only seen around one hit, `!type:CFFillEffect` in an effect list. A cloud of gas is `CFBreathGas` |
| A potion that works when thrown | `CFSmashPotion` beside `CFHealConsumable`. `CFSmashPotionSystem` heals a creature it hits, or leaves a `CFHealingPuddle` |
| Mobs that wander in over a round | `CFWildSpawner` in a gameMap's station `components`, with an `entityTable` (see `Prototypes/_CF/Maps/dragonruntest.yml`). `CFWildSpawnerSystem` spawns one roll every `interval` on a listed tile, away from players, up to `maxAlive` |
| A chasm creatures can slip at and grab the edge of | `CFChasmEdge` on the chasm (`grace`, `grabDc`, `leapFeet`). `CFChasmEdgeSystem` takes over stock's fall for anything with `MobState`; items still drop at once |
| A monster that guards one place | `CFGOAPLair` on its brain. See "Lairs" in `goap.md` |
| Something that trips whoever lingers on it (broken glass) | `CFBrokenGlass` (`touchTime`, `dc`, `criticalDamage`, `damageType`): after that long in real contact, not the flanking sensor, a Reflex save each time, prone on a failure and cut on a critical failure (`CFBrokenGlassSystem`). Never stock `StepTrigger` with `Slippery` on a creature-sized hazard: its whole-entity bounds take in the 2.5 tile sensor |
| A creature that builds traps | `CFTrapLayer` with a hazard prototype, and `CFTrapLayerSystem.TryLay`. The trap takes the builder's faction, so allies never set it off. Do not make an AI walk around one. |
| Locks on doors and containers | Add a grade as a second parent: `parent: [ WoodDoor, CFLockSimple ]`, with `forceDc` and `keyId` on `CFLock`. See `Resources/Prototypes/_CF/Entities/Objects/Tools/locks.yml`. `CFLockSystem` blocks stock lock toggles and opening a locked door; the stock `Lock` alone does not stop a door. |
| Sending a character back to level 1 on the body it has | `CFCharacterResetSystem.ResetToLevelOne` (`Content.Server/_CF/Character/`), after asking `CanReset`. It removes every CarpFinder component the body's prototype lacks, deletes the build's actions, and runs `ApplyBuild` again. A new component on a player's body that is about the player or the world and not the build (a party, a cooldown, what it has identified) must be named in its `Kept` list, or a Phylactery deposit wipes it. `CFPhylacteryTest` compares a reset character with a new one |
| A grant that hands out an item | Return at once when the mob has `CFRebuildingComponent`, as `CFGrantItem` and `CFGrantInnovationWeapon` do: the build is being run again on a body that already has the item |
| XP for one character, not shared with its party | `CFExperienceSystem.GrantSoloXp(mob, amount, bypassModifiers: true)`. Shared XP stays `AwardAccomplishment`, `AwardCreature`, `AwardHazard` |
| XP shared with a party (a kill, a hazard, a quest) | `CFExperienceSystem.AwardCreature`, `AwardHazard`, `AwardQuest`, `AwardAccomplishment`. They go to the doer (the owner, for a companion's kill) and every living party member within `cf.xp_share_range` tiles (60) on the same map (`Recipients`), are worked out from those members' highest level (`CFExperienceAwards.CreatureXp`, `HazardXp`, `QuestXp`), and shrink above four of them (`PartySizeMultiplier`: `cf.xp_party_scaling` is `pf2e`, 4/N, by default, or `flat` with `cf.xp_party_flat_percent`). Never give a quest or a creature a flat XP number |
| Something that counts kills | Handle the broadcast `CFCreatureSlainEvent` (`Target`, `Killer`, `Level`), raised by `CFExperienceSystem` after a defeated creature's XP. Only that system may answer `CFCreatureDefeatedEvent` on the creature |
| Every coin a character carries, not only the wallet's | `CFWalletSystem.Carried` and `CarriedCoins`: wallet, hands, pockets, and bags inside bags. `Total` is the wallet alone |
| Data kept in the database between rounds | An entity in `Content.Server.Database/Model.CF.cs`, set up in `ModelCF.OnModelCreating`, with its queries in `Content.Server/_CF/Database/ServerDbBase.CF.cs` and `ServerDbManager.CF.cs`. Make the migration with `Content.Server.Database/add-migration.ps1 <Name>`, which needs `dotnet tool install --global dotnet-ef --version 10.0.6`. A query that reads, changes and saves does it in one method, so the steps cannot come apart. `Content.Server.Database` cannot see `Content.Shared`, so rules stay out of the model |
| A window that shows each player something of their own | Send it to that player with `UserInterfaceSystem.ServerSendUiMessage(entity, key, message, actor)` and read it in the client's `ReceiveMessage`, as the Phylactery does. `SetUiState` is one state for everyone looking at the entity |
| Banked XP and coins, and what a deposit costs | `CFPhylacteryRules` (`AfterFee`, `Fee`, `ApplyLazyDecay`, `NextPercent`, `UntilDecay`, `TotalXp`). Soul Decay takes 1% more each day since the timer was restored, and is never on a timer itself: it is worked out when a vault is read or written |
| A quest | A `quest` in `Resources/Prototypes/_CF/Quests/quests.yml` with a `level`, a `tier` (`Minor`, `Moderate`, `Major`), `reward` in copper, and `items` to bring (each `name`, `amount`, and `entities`, which match children too, or a `whitelist`), `kills` to make (`name`, `amount`, `entities`), or both. No XP number: `CFExperienceAwards.QuestXp` scales the tier by the level. A fetch quest asks only for stock toys and plushies nobody sells, gives in a loadout or crafts (`CFQuestBoardTest.NoQuestItemCanBeBoughtGivenOrCrafted`), and taking it puts the item in the next generated site's crate (`CFQuestBoardSystem.TakeSeeds`; `seed: false` for an item found another way). It must pay more than its goods are worth. A board that posts only some quests sets `pool` on its `CFQuestBoard` |
| New crafted item | Add a `craftingRecipe` in `Resources/Prototypes/_CF/Crafting/recipes.yml` with a `category` (`CFRecipeCategory`: Tools, Materials, Weapons, Armor, Clothing, Bags, Building, Food, Farming, Alchemy, Goods, Runes). A common level 0 recipe needs nothing more: the handbook of its category (`CFFormulaBook<Category>`, `categories` on `CFFormula`) teaches it. Above level 0 it also needs a `CFFormula<Id>` item in `Entities/Objects/Formulas/formulas.yml`. Level and rarity come from the result's `CFItem`. Formula prices are the Player Core table by item level. A new station is a `CFBaseWorkbench` child with a `recipeTags` tag. `CFCraftingTest` fails a recipe with no bench or no handbook |
| New monster | Follow `importcreatures.md`. Give it a file of its own in the folder of its creature type under `Resources/Prototypes/_CF/Entities/Mobs/Creatures/`, put that type on `CFTrait`, and set the printed stats from Archives of Nethys. Set `diesAtZeroHp: true`. Give it a `GhostRole` name and description, so a player can take it. Parent `CFBaseCreature` for an animal body, or list a stock body first and `CFBaseMonster` second. That base gives the brain, faction, harvesting and death at 0. |
| A random adventure, or a new kind of generated site | An `adventure` in `Prototypes/_CF/Adventure/adventures.yml` naming a `planet` and a `site`. A site is an `adventureSite` in `sites.yml` with a `generator`: `!type:CFCaveGenerator`, `CFRoomsGenerator` (dungeon, crypt), `CFHousesGenerator` (village), `CFForestGenerator`. A layout is a pure shaper filling a `CFSiteShape`; ask `CFSiteShape.SafeToBlock` before placing anything solid. See `adventures.md` |
| A kind of room in a generated site, and its furniture | A `siteRoom` in `Prototypes/_CF/Adventure/site_rooms.yml` with `items` by `spot` (`Wall`, `Corner`, `Centre`, `Anywhere`, `WallMount`, `Row` with `inset`), `floors` and `lootCrate`. `CFRoomDresser` sets it out. `beside` things (chairs) face what they are beside, and `facing: Out` or `In` turns an item by its wall (a bookshelf's back to it): only for four-direction sprites (`CFSiteRoomTest`). A hand-mapped room is a stock `dungeonRoom` tagged `CFDungeonPrefab` or `CFCryptPrefab` |
| Treasure from an encounter, and art objects | `CFAdventureSiteSystem.FillCrate` splits GM Core's treasure into coins and a crate of the site's `loot` and `art`, at item level up to party level + 1. Art objects are in `Entities/Objects/Economy/art.yml`, priced as GM Core's art object grades |
| A generated site that is dark inside, with no daylight or weather | `roofed: true` on its `adventureSite` (walled-in sites only). `CFAdventureSiteSystem.Roof` sets stock's roof flag on its floor and walls. Any tile can be roofed with `SharedRoofSystem.SetRoof` on a grid's `RoofComponent`: the client draws it without ambient light and `CFLightSystem` counts it as darkness |
| Grass, flowers, bushes or pebbles strewn over a generated site | A `siteDecals` in `Prototypes/_CF/Adventure/site_decals.yml` (`layers`, each with `decals`, `chance`, `tiles`, `clumpFrequency`), named by the site's `decals`. `CFAdventureSiteSystem.Decorate` lays them. Crystall Edge's extra nature decals are in `Decals/nature_ce.yml`, CP14's in `Ported/Decals/` |
| A mineshaft, a building or anything else dug into the rock off a cave | `annexes` on the `CFCaveGenerator`: `!type:CFMineshaftAnnex` or `!type:CFCaveBuildingAnnex` (`Content.Shared/_CF/Adventure/Generation/CFCaveAnnex.cs`), dug by `CFCaveAnnexShaper`. What it digs is `CFSiteShape.Annexed`, which the entrance, encounters and core keep out of. See "Mines off a cave" in `adventures.md` |
| A dungeon in several parts, one after another (a village, a forest, a mine, a cave, a crypt, a boss) | An `adventureSite` with `!type:CFMegaGenerator` and `stages`, each an existing site with its `reach`, `gap`, `link` (`Road`, `Mineshaft`, `Breach`, `Corridor`) and `encounters` (`Adventure/mega.yml`). The end is a `CFLairGenerator` site: a rest room with a bonfire and supplies, and a boss spawner from `bosses` far enough away. See "Mega dungeons" in `adventures.md` |
| A building with upper storeys or a basement in a generated site | `CFSiteShape.Levels` (one shape per depth, −1 a basement), filled by `CFHouseShaper` (`CFHouseShaper.Storeys`, `.Basements`, `.Roofs`, `.Bridges`, `.Plans`). A caller that wants them passes `upperLevels` to `CFAdventureSiteSystem.GenerateOn` or `BuildStage`, and reads the level maps from `CFSiteLayout.LevelMaps`. Only planets and the mega village ask. Levels are maps holding anchored grids, linked on `CFPlanet.Network`. A building from a hand-drawn plan is a `buildingPlan` (`Adventure/building_plans.yml`), checked by `CFBuildingPlans.Validate`. See "Storeys, balconies and bridges" and "Floor plans and basements" in `adventures.md` |
| A door a generator places | `shape.Place` with no rotation: `CFAdventureSiteSystem.Lay` turns every door to sit in its wall (`CFSiteShape.DoorRotation`, the way through being the axis with more open tiles; a wall placed on a floor tile is not open) |
| Earth on a cave floor that should look raised | `patchCliff`, `patchCliffOuterCorner` and `patchCliffInnerCorner` on the `CFCaveGenerator` (the `CFEarthBank*` pieces). `CFCliffRim.Pieces(high, low)` says where cliff pieces go round any high ground |
| A floating island grid that should look like one: a cliff face round its rim | `CFIslandCliffs` on the grid. `CFIslandCliffsSystem` sets the pieces at map init (`Structures/Adventure/island_cliffs.yml`). A grid in the sky also needs `Gravity` with `inherent: True` |
| An airship moored at a dock when the round starts | A `CFAirshipBerth` marker in the map file, on the map and not the island, where the middle of the ship goes. The ship takes the marker's rotation: unturned its bow is north, and a small airship is walked aboard from its starboard side, east. `CFAirshipBerthSystem` loads `path` at map init (a file from `savemap` or `savegrid`). A new ship is a child marker with its own `path`. The ship is not a station grid, so spawn points on it are not used. A `GridSpawn` grid that landed on the berth is moved clear (`ClearBerth`). `CFSkyCastleTest` checks each berth |
| Something that pushes an airship every way and turns it, with no power | `CFAirshipWing` on the part (`thrust` per direction, `angularThrust`), as the airship wings have. `CFAirshipWingSystem` adds to stock's `ShuttleComponent` totals while it is anchored, so it needs no `Thruster`, draws no plume and burns nothing. A wing pushes a tenth as hard as a thruster and turns a fortieth as hard as a gyroscope (the user's choice, 7 December 2026) |
| A grid that must not move when an airship rams it (an island, a castle level, a sky ruin) | `CFAnchoredGrid` on the grid (`CFAnchoredGridSystem.Anchor` from code): its shuttle is switched off, which makes its body static, and stays off after FTL. Never on an airship. A level in the sky is a map holding such a grid, never a map that is a grid: the engine checks no grid against a map-grid, so ships flew through one. `.agent/port-scripts/zlevel_grids.py` converts a level saved that way |
| A gate where an airship docks to a quay or to another airship | `CFAirshipDock` (`Entities/Structures/Airships/airship.yml`): a CF door with stock's `Docking`, no power, bolts or wires. Its clamp is drawn on the tile outside, south at rotation 0, and that side must face the other dock. Everything else is stock's `DockingSystem` (`CanDock`, `Dock`, `Undock`). Light and sight pass it. `CFDockListSystem` puts a dock placed mid-round on every helm's list. `CFAirshipDockTest` |
| An airship changing z-level, or its speed mode | `CFAirshipHelmSystem` (`Content.Server/_CF/Adventure/`): `TryBegin(console, user, up, out refusal)` starts the 3 second climb (`CFAirshipClimbComponent` on the ship), `Blocked(ship, targetMap)` says whether floor of another grid lies where the ship would come, `SetMode(ship, mode)` and `EnsureHelm` set the speed mode (`CFAirshipHelmComponent` on the ship, written to stock's `ShuttleComponent.BaseMaxLinearVelocity`). A grid that changes level must call `CFSharedZLevelsSystem.ResyncChildren`, or what rides it keeps its old `CurrentZLevel`. The buttons are `CFHelmControls` on the client, which sends `CFAirshipLevelMessage` and `CFAirshipSpeedMessage` on stock's `ShuttleConsoleUiKey.Key`. `CFAirshipLevelTest` |
| An airship a player can call for themselves | An `airship` prototype in `Prototypes/_CF/Adventure/airships.yml`, listed by the `CFAirshipYard` console. `CFAirshipYardSystem.TryCall` sets it flush against the console's grid, one to a player (`CFCalledAirshipComponent`, `HasAirship`). `CFAirshipBerthSystem.TryLoad` loads any saved airship onto a scratch map |
| Any generated map | Call `CFOutdoorsSystem.ApplySkyWorld(map)` first. CF takes place in the sky, on floating islands with airships, not in space, so every generated map needs the breathable air and `Sky` parallax from the `CFSkyWorld` prototype. |
| Who can hurt whom | `CFFactionSystem.CanHarm` and `GetAlliance`. Do not read factions or parties yourself. Two players never hurt each other in one party, and in two parties only while both have PvP on (`CFPartySystem.Pvp`, `SetPvp`; the party menu's switch is `CFPartyMenuServerSystem.SetPvp`). `!CanHarm` therefore covers every stranger with PvP off: for "is in my party" ask `GetAlliance(...) == CFAlliance.Party`, as `CFSaddlebagsSystem.MayOpen` does |
| Putting creatures in a party, or asking who is in one | `CFPartySystem` (`Content.Shared.CF.Party`): `Join`, `JoinWith`, `Leave`, `SameParty`, `PartyOf`, `Members`, `TryFindByName`, `LeaderOf`, `SetLeader`. A companion is in its owner's without being told. What a player may do from the party menu (invite, remove, new party, a job's party) is `CFPartyMenuServerSystem` on the server |
| Whether a body is a player's character | `CFPlayerCharacterComponent`, which only spawned characters have |
| Something a job gives its character at spawn | A component in the job's `special` (`AddComponentSpecial`), read in `CFCharacterSpawnSystem.OnPlayerSpawnComplete`: `CFJoinsParty`, `CFStartingXp`, `CFShopAccess` |
| A spell or action that must not be aimed at friends, or only at them | `filter` on `CFTargeting`: `Enemies` (the default), `Allies` or `All`. The client does not outline or pick what `CFEffectSystem.CanTarget` refuses, and the server leaves such a cast unhandled so it costs nothing |
| A player's body that is going away | `CFPlayerBodySystem.ReleaseBody` drops everything it wore and held, then deletes it, and the job slot comes back. `ReleaseBodiesOf(user)` finds them by player. `DropBelongings` alone for the drop |
| What a level asks for, and checking a level's picks | `CFLevelUp` (`SlotsAt`, `FeatOptions`, `SkillOptions`, `NewSpellSlots`, `NewOptionSlots`, `Unfilled`, `TakeLevel`). The server takes a level through `CFExperienceSystem.TryLevelUp`. Never level a character from `AddXp` |
| What a monster gives when harvested | `parts` on its `CFHarvestable` (any stock `ToolRefinable` or `Butcherable` list is taken over). Every harvest also gives `CFMonsterParts`, and the body is removed, not gibbed. The value comes from its level through `CFHarvestRules`: never price parts by hand |
| A shopkeeper with no player, who stands in for a merchant | `CFShopkeeper` on the mob (`markup`, `greetings`, `idle`, `farewells`, `leave`, all lines as locale ids) and `CFShopkeeperSpawn` on the spawn point (`CFSpawnPointMerchant` has it). `CFShopkeeperServerSystem` keeps one on each station's merchant spawn point while no merchant is in the game (`MerchantPlaying`), sends him off in smoke when one joins (`StartLeaving`), and has him talk at most once a `lineCooldown`. A sale at a markup is `CFShopSystem.Buy(user, lines, percent)`, priced with `CFCoins.Markup`. Nobody can harm one (`CFFactionSystem.CanHarm`). He strolls on a GOAP brain with only `Idle` and `GoHome`, paused while his shop is open, and `isSSD: false` keeps stock's sleep icon off him. Urist ShopKeeper is `Entities/Mobs/CFShopkeeper.yml` |
| Money | Coins in a wallet. `CFCoinSystem.Total`, `TrySpend` (makes change) and `Pay`. `CFWalletSystem.Total` on the client. An item's full worth is `CFMerchantSystem.Worth(item)`; buyers pay a share of it (`CFCoins.Share`). Set `fullResale: true` on `CFItemPrice` for treasure (gems, art objects, monster parts): the cleanup keeps it |
| Which filter of the merchant shop lists an item | Worked out by `CFShopView.Category` from its components; an item with `fullResale` that is no stack is Treasure. Where that guesses wrong, set `category` on `CFItemPrice` (`CFShopCategory`: a full quiver is `Ammunition`, a plushie `Fun`). An item with no price cannot be bought. `CFShopCategoryTest` |
| Languages | `CFLanguageSystem.Understands`, `TryGetSpoken`, `TrySpeak`. A creature with no `CFLanguages` understands everything |
| Skill proficiency rank | `CFDefense.SkillRank(prototypes, combat, skill)` |
| Area tiles (burst, cone, emanation, line, square) | `CFAreaGrid.Collect` (`Content.Shared.CF.Effects.Areas`), 1 tile = 5 ft |
| Damage type data (SS14 type, colour, hit sound) | `cfDamageType` prototypes, resolved with `CFDamageTypes.TryResolve` (`Content.Shared.CF.DamageTypes`). Matching ignores case and checks aliases, so `slashing` resolves to `Slashing`. |
| A line drawn from the caster to its target, and on to each further target (Electric Arc's lightning) | `CFBeamVisual` on the spell's action with a `beam` entity that has `CFBeamVfx` (`states` played once over `duration` while it fades), such as `CFVfxLightningBeam` in `Entities/magic.yml`. `CFVfxSystem.Beam` spawns it from `CFEffectSystem.DeliverToTarget`, and the client tiles it (`CFBeamVfxVisualsSystem`) |
| A sigil drawn on the ground for a while, under whoever stands on it | `CFSigilVfxSystem.Spawn(prototype, coordinates, whole)` with an entity that has `CFSigilVfx` (`appear`, `hold` and `vanish` state lists), such as `CFVfxEvilSigil` in `Entities/magic.yml`; `End` makes it come apart sooner. The client steps the sprite (`CFSigilVfxVisualsSystem`). The phylactery's ritual uses it |
| A spell's sound | Nothing, for most: `CFVfxSystem.Cast` plays `CastSound`, which is the `spellSound` of the `cfDamageType` the spell deals, else a sound by trait (`TraitSounds` in `CFVfxSystem`), else a plain arcane one. A spell that should sound like itself gets `CFSpellSound` on its action: `cast`, `impact` (heard on the creature it lands on, where a bolt arrives, or where an area starts) or `silent: true`. See `Spells/3/CFFireball.yml`. A Subtle spell makes none. `CFSpellSoundTest` checks every spell's sound file exists |
| Sparkles on a creature for magic or healing | `CFVfxSystem` (`Cast`, `Targeted`, `Healing`). `CFEffectSystem.Heal` already plays them |
| How long an NPC hesitates before attacking | `thinkingTimer` on `CFCombatant`. A test that attacks with a mob that has no player needs `thinkingTimer: 0`, or its first attempt only starts the timer |
| The cost icon on an action's HUD button (one, two, three, one to three, free, reaction) | A spell's goes up one step while its caster has a spellshape on (`CostIcon(action, user)`). Worked out by `CFActionPoolSystem.CostIcon` from the radial slot, the spell's catalog cost, its `CFModeChoice` modes and its bolts, and drawn by `CFActionOverlay` from `Textures/_CF/Actions/Icons.rsi`. An action in the `Free` group that pays in its own system sets `costIcon` on its `CFRadialSlot` (the basic actions: `One`), or `None` when it costs no actions (Reload, Refocus) |
| A spell's icon | A state in `Textures/_CF/Actions/Spells/<rank>.rsi`, named as the spell in lowercase with no spaces, listed in that RSI's `meta.json` with its credit, and named by the spell action's `Sprite` |
| A colour on the screen that should follow the UI theme | A sheetlet with `[CFSheetlet]` under `Content.Client/_CF/Stylesheets/Sheetlets/`, reading `NanotrasenStylesheet.Theme`, for anything styled by class. A control that draws its own boxes, as the CF HUD does, takes them from `CFHudPalette` (`Frame`, `Well`, `Backdrop`) and listens to `CFHudPalette.Changed`. Never a hard-coded frame or backdrop colour. Colours that mean something (hit point red, good and bad, the deck's tabs) stay fixed |
| A window that must fit a small screen (a Steam Deck is 1280 by 800, 1024 by 640 at 125% UI scale) | Give it `SetSize` for its usual size and a `MinSize` no larger than 760 by 520, never a large `MinWidth` and `MinHeight`, and call `CFWindowFit.Fit(this)` from `Opened`. `CFSmallScreenTest.FindOutside` lists what reaches past a window's edge: lay the window out at both sizes in a test, as `CFSmallScreenTest` and `CFSmallScreenSheetTest` do |
| Picking a colour in the UI | `CFColorPicker` (`Content.Client/_CF/UserInterface/ColorPicker/`): set `Color`, listen to `OnColorChanged`, and give it `Constrain` to keep to a range. Its grid of saved colours is the client setting `ui.color_picker_saved` (`CFSavedColors`), shared by every picker and kept between sessions: click an empty slot to save, a filled one to use it, right-click to empty it. Never keep such state in a system |
| A window that can move to a real desktop window, for a second monitor | Derive from `CFPopOutWindow` (`Content.Client/_CF/UserInterface/PopOut/`) and point `PopOutContent` at the control that moves. Listen to `OnFinalClose`, not `OnClose`, and take the content back there if it must live on. `CancelClose` asks about unsaved changes for both windows, `ForceClose` skips it. A bound user interface opens one with `CFPopOutHelper.CreatePopOutableWindow`. A small header button beside the close button has the `CFPopOutHelper.HeaderButtonStyleClass` style class. A window opened from inside popped-out content (a popup, the save question) still opens in the game window |
| A new UI theme | A `styleTheme` in `Resources/Prototypes/_CF/Interface/style_themes.yml`, its name as `style-theme-<id>` in `options-menu.ftl`. Hearthwood, ours, is the default (`ui.style_theme`) and comes first by `order`. Starlight's 16 are copied unchanged; their textures stay under `Textures/_Starlight/Interface/StyleThemes/`. `CFStyleThemeTest` builds every one |
| A new body sprite, or clothes that sit wrong on one | Add the body to `BODIES` in `.agent/port-scripts/displacements.py` and run it (`--preview <dir>` to look first). It writes the clothing maps and, where the eyes are off the stock row, an eyes organ: list the `CFInventory*` entity as the appearance's first parent and the organ as its `Eyes`. `CFDisplacementTest` checks them. See "Displacement maps" in `ss14.md` |
| How big a character is drawn | `CFBodySize` (`Of`, `Clamp`, `Centimetres`, `Kilograms`) from `Height` and `Width` on the build, within its `CFSize`. `CFBodySizeComponent` on the body, which the client scales the sprite by. Never read the build's numbers without `Of`: they come from a client |
| A marking, colour or body sprite in the character editor | The Body tab (`Content.Client/_CF/Lobby/UI/Body/`), through `CFOrganBodyEditorBackend` over the stock `MarkingsViewModel`. A whole-body section beside the marking groups is `CFBodyTab.AddSection` |
| Something in the lobby, or a window over it | The lobby is our overlay of `LobbyGui` (`Content.Client/_CF/Lobby/UI/`), styled by `CFFlatLobbySheetlet` (`LobbyCard`, `LobbyTopBar`, `LobbyBarButton`, `HubPanel`). Character setup is a window (`LobbyUIController.OpenCharacterSetupWindow`), never a second lobby screen. A menu under a button is `CFDropdownButton` (`SetContent`). See `lobby-overlay.md` |
| A button on the screen, beside the temperature and pressure icons, for something a player toggles or does now and then | A clickable `alert` in `Resources/Prototypes/_CF/Alerts/alerts.yml` with a `clickEvent` (a `BaseAlertEvent` subclass), shown and cleared by its system with `AlertsSystem.ShowAlert` and `ClearAlertCategory` only while it has something to do. Sleep, Wake and Look up are there (`CFRestAlertSystem`, `CFSharedZLevelsSystem.RefreshLookAlert`). Do not add such a thing to the hotbar: players find it too full |
| Bringing the dead back, or saving a creature the moment before it dies | `CFDyingSystem.Resurrect(target, fullHp)` raises a dead creature. `CFAboutToDieEvent` is raised on a creature just before death: a handler that sets `Cancelled` has already put it on its feet. The Resurrection Gem (`CFResurrectionGem`, `Entities/Objects/Magic/resurrection_gem.yml`) uses both through `CFResurrectionSystem` on the server: `TryBegin` (the ritual), `Apply` (the roll and its four results), `TryBestSkill`, `CanRaise`. Only a body with `CFPlayerCharacter` is raised |
| A spell that makes an item for coins | `!type:CFConjureItemEffect` (`prototype`, `copper`, `minLevel`), answered by `CFResurrectionSystem.TryConjure` (Resurrect, `Spells/5/CFResurrect.yml`). A ritual is a `cfSpell` with the `Ritual` trait and no traditions |

**Porting from crystall-punk-14:** rename every type, file, prototype id and component to the `CF` prefix, use the `Content.*.CF.*` namespace (their `_CP14` folder becomes our `_CF`, but the namespace has no underscore), drop `readonly` from `[Dependency]` fields, and make those classes `partial`. Keep their textures under `Resources/Textures/_CP14` with the original `meta.json` license.

**Prefer not editing upstream (non-`_CF`) files.** When a change in upstream code is unavoidable, wrap it:

```csharp
| The price of a raw material or trade good | The table in `.agent/port-scripts/trade_prices.py`, then run it. Prices are from Kris's Compendium of Trade Goods, used with Kris's permission (credit him, never use its art): look the good up in `.agent/kctg-trade-goods.txt` first. A stack prototype's price is for the whole stack it spawns, and the script multiplies the bigger stacks |
// CarpFinder: reason for the edit
... changed multiline ...
... code ...
// CarpFinder end

// or
changed inline 1-line edit // CarpFinder: reason for the edit
```

Never add `// CarpFinder` comments for `using` blocks.

**Inputs.** Changed by the user on 24 November 2026: CarpFinder may have keys of its own. An action used in a fight that has no stock input gets a key function in `CFKeyFunctions` (see "Keys of our own" in `codebase.md` for the five places it is wired), not a button on the HUD. Anything aimed at a creature or an item outside a fight is a right-click verb (`CFSkillActionSystem`). Do not rebind or remove a stock key. Alt+Z performs a Swashbuckler's finisher, and Z on the held weapon chooses which.

**Preferred overlay pattern:** keep stock Lobby/UI (and similar) files identical to upstream; put replacements in `_CF/` and exclude the stock compile/XAML entries from the project file. See `lobby-overlay.md`.

## ECS Architecture

- **Components**: Pure data containers — no logic

```csharp
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CFExampleComponent : Component
{
    [DataField]
    public string SomeField = string.Empty;

    [DataField, AutoNetworkedField]
    public int NetworkedValue;
}
```

- **Systems**: All logic lives here

```csharp
namespace Content.Shared.CF.Example;

public sealed partial class CFExampleSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    [SubscribeLocalEvent]
    private void OnSomeEvent(Entity<CFExampleComponent> ent, ref SomeEvent args)
    {
        // logic
    }
}
```

- Use `[Dependency]` for dependency injection **without** the `readonly` keyword.
- Use `[Dependency] EntityQuery<T>` for performance-critical component lookups.
- All classes that use `[Dependency]` should be `partial`.

**Event subscriptions:** put `[SubscribeLocalEvent]` / `[SubscribeNetworkEvent]` / `[EventSubscription]` (= SubscribeAllEvent) on the handler method itself — comp/event are inferred from the signature. Don't call `SubscribeLocalEvent<...>()` in `Initialize()`. Use `[SubscribeLocalEvent(before: [typeof(X)], after: [typeof(Y)])]` for ordering. Fall back to a manual `Subscribe*Event()` call only where the attribute can't work: generic systems, `UIController`s, lambda handlers, conditional subscriptions.

**Critical ECS rules:**

- Never store mutable state inside systems — it is not saved/loaded with the game save. All persistent data belongs in components.
- Before subscribing a `Comp+Event` pair (attribute or manual call), verify it is not already subscribed — the engine throws on duplicate subscriptions.
